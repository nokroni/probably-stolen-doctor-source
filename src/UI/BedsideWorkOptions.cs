using System;
using ProbablyStolenDoctor.Clinic;
using ProbablyStolenDoctor.Host;
using UnityEngine;

namespace ProbablyStolenDoctor.UI
{
    public sealed partial class BedsideView
    {
        private string ShortcutCaption(Shortcut shortcut) => Texts.T(shortcut switch {
            Shortcut.Cuff => "Pressure cuff", Shortcut.Pulse => "Check pulse",
            Shortcut.Chart => "View chart", Shortcut.Tracing => "Acquire 12-lead",
            Shortcut.Scan => "Ultrasound", Shortcut.Lab => "Chemistry",
            Shortcut.Pump => "Pump / blood", Shortcut.Oxygen => "Attach oximeter",
            Shortcut.Monitor => "Monitor", Shortcut.Medicine => "Medicine list", _ => "Empty slot"
        });

        private void DrawWorkPreferences(bool active)
        {
            // The calendar occupies the center rail between visits.
            bool compact=VacantPreferences && !string.IsNullOrEmpty(_calendarPrepNotice);
            Rect Cell(int index) => compact ? new Rect(20+index%3*135,140+index/3*43,130,38) : WorkButton(index);
            bool pick = _workArea == WorkArea.Shortcuts;
            if (pick)
            {
                DrawSingleLineStatusPlate(new Rect(20,99,252,31),Format("Choose shortcut {0}",_workSlot+1));
                if (Control(new Rect(279,99,141,31),Texts.T("Cancel"),active)) _workArea=WorkArea.Preferences;
                for (int i=0;i<=(int)Shortcut.None;i++)
                {
                    var choice = (Shortcut)i;
                    if (Control(Cell(i),ShortcutCaption(choice),active && _shortcuts[_workSlot]!=choice))
                    {
                        int swap=choice==Shortcut.None ? -1 : Array.IndexOf(_shortcuts,choice);
                        if (swap>=0) AssignShortcut(swap,_shortcuts[_workSlot]);
                        AssignShortcut(_workSlot,choice);
                        _workArea=WorkArea.Preferences;
                    }
                }
                return;
            }
            DrawSingleLineStatusPlate(new Rect(20,99,400,31),Texts.T("Pick a slot to change its shortcut."));
            for (int i=0;i<_shortcuts.Length;i++)
            {
                if (!Control(Cell(i),(i+1)+" · "+ShortcutCaption(_shortcuts[i]),active)) continue;
                _workSlot=i;
                _workArea=WorkArea.Shortcuts;
            }
            void Toggle(int index,int flag,string on,string off)
            {
                int pitch = compact ? 202 : 228;
                var rect = new Rect(20+index%2*pitch,183+index/2*43,pitch-5,38);
                if (!Control(rect,Texts.T(WorkFlag(flag) ? on : off),active)) return;
                _workSettings^=flag;
                SaveWorkOptions();
            }
            Toggle(0,ManualRescue,"Emergency · manual","Emergency · auto");
            Toggle(1,HideGuidance,"Guidance · off","Guidance · on");
            Toggle(2,ShowPinned,"Quick care · pinned","Quick care · contextual");
            Toggle(3,QuietPaper,"Filing animation · off","Filing animation · on");
            if (Control(Cell(9),Texts.T("Pin Quick care action"),active)) OpenQuickCare(QuickPanel.Pins);
            if (Control(Cell(10),Texts.T("Restore defaults"),active))
            {
                AssignShortcut(0,Shortcut.Cuff);
                AssignShortcut(1,Shortcut.Tracing);
                AssignShortcut(2,Shortcut.Chart);
                _workSettings=0;
                SaveWorkOptions();
                SetQuickPin(QuickDressing);
            }
            if (Control(Cell(11),Texts.T("Done"),active)) ChooseArea(WorkArea.Site);
        }

        private void SaveWorkOptions()
        {
            if (_shopContext) ModHelper.SetModDataInt(DoctorMod.ModId,WorkSetting+"options",_workSettings);
        }

        private void AssignShortcut(int index,Shortcut shortcut)
        {
            _shortcuts[index]=shortcut;
            if (_shopContext) ModHelper.SetModData(DoctorMod.ModId,WorkSetting+index,shortcut.ToString());
        }

        private void DrawWorkShortcuts(bool active)
        {
            if (_selectedPart!=BodyPart.None || WorkBusy || _session.PowerNeedsIsolation ||
                _workArea!=WorkArea.Site) return;
            DrawSingleLineStatusPlate(new Rect(20,100,193,31),Texts.T("Shortcuts"));
            for (int i=0;i<_shortcuts.Length;i++)
            {
                var target = WorkButton(i);
                var action = _shortcuts[i];
                if (action==Shortcut.None) continue;
                if (action==Shortcut.Tracing) { DrawChestTwelveLead(target,active); continue; }
                if (action==Shortcut.Scan || action==Shortcut.Lab)
                {
                    WorkTest(target,action==Shortcut.Scan ? CriticalAction.Scan : CriticalAction.SampleChemistry,active);
                    continue;
                }
                string issue=action switch {
                    Shortcut.Cuff=>EquipmentIssue(ClinicalAction.MeasureCuff),
                    Shortcut.Oxygen=>EquipmentIssue(ClinicalAction.AttachOximeter),
                    Shortcut.Pump=>WorkPumpIssue,
                    Shortcut.Monitor=>_model<2 ? MonitorIssue : null, _=>null
                };
                if (!Control(target,ShortcutCaption(action),active && !(action==Shortcut.Oxygen && _session.View.OximeterConnected),
                    issue,tone:ControlTone.Assessment)) continue;
                switch (action)
                {
                    case Shortcut.Cuff: WorkCuff(); break;
                    case Shortcut.Pulse: WorkSensor(ClinicalAction.AssessPulse); break;
                    case Shortcut.Chart: OpenWardChart(); break;
                    case Shortcut.Pump: OpenWardInstrument(WardInstrument.Pump); break;
                    case Shortcut.Oxygen: WorkSensor(ClinicalAction.AttachOximeter); break;
                    case Shortcut.Monitor: OpenWardInstrument(WardInstrument.Diagnostics); break;
                    case Shortcut.Medicine: OpenQuickCare(QuickPanel.Medicines); break;
                }
            }
            if (_session.CompletedBodyExam != null) DrawWorkExamLink(new Rect(20,187,450,39),active);
        }

        private bool ContextualQuickCare()
        {
            if (!Workflow) return true;
            if (WorkBusy || AccessoryAtSite || _session.View.CuffMeasuring || _session.PowerNeedsIsolation ||
                _workArea!=WorkArea.Site) return false;
            if (WorkFlag(ShowPinned) || _selectedPart==BodyPart.None && QuickPinned!=QuickDressing) return true;
            if (QuickPinned!=QuickDressing)
                return _selectedPart is BodyPart.LeftForearm or BodyPart.RightForearm && !_session.View.HandsBusy &&
                    _session.ShowEpinephrineShortcut && QuickPinned==ClinicSession.EpinephrineKey;
            var sites=QuickDressingSites();
            return sites.Count>0 && (_selectedPart==BodyPart.None || sites.Contains(_selectedPart));
        }
    }
}
