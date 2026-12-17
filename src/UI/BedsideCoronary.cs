using ProbablyStolenDoctor.Clinic;
using UnityEngine;

namespace ProbablyStolenDoctor.UI
{
    public sealed partial class BedsideView
    {
        private void DrawCoronaryChest(Rect rect, bool active)
        {
            if (_session.TamponadePending || _session.ChaseSealScanDue)
            {
                DrawTamponadeCare(rect,active);
                return;
            }
            // A disabled treatment name gives away the case just as readily
            // as an enabled one. Keep rescue and complication controls separate.
            if (!_session.CoronaryTreatmentLicensed || _session.CoronaryReperfused) return;
            if (_session.CoronaryTreatmentRunning)
            {
                ReadableLabel(rect,Texts.T("Reperfusion underway. Keep the ECG connected."),_small);
                return;
            }
            if (_session.PrintAge < 0) return;
            const CriticalAction action = CriticalAction.Reperfuse;
            string issue = CriticalEquipmentIssue(action) ?? _session.CriticalActionIssue(action,_selectedPart) ??
                EquipmentIssue(ClinicalAction.ChargeDefibrillator);
            var confirm = WardSiteField(new Rect(425,452,368,42));
            if (_selectedTreatment == action)
            {
                if (Control(new Rect(rect.x,rect.y,122,rect.height),Texts.T("Cancel"),active))
                    _selectedTreatment = null;
                if (ProcedureControl(new Rect(rect.x+128,rect.y,rect.width-128,rect.height),Texts.T("Confirm reperfusion"),active,issue))
                {
                    _selectedTreatment = null;
                    RunCritical(action);
                }
            }
            else if (ProcedureControl(rect,Texts.T("Start reperfusion"),active,issue))
                _selectedTreatment = action;
            if (issue != null) ReadableLabel(confirm,Texts.T(issue),_small,fit:WardUpright);
        }

        private void DrawTamponadeCare(Rect rect,bool active)
        {
            if (_session.TamponadeRepairInProgress)
            {
                ReadableLabel(rect,Texts.T(ClinicSession.TamponadeRepairRunning),_small);
                return;
            }
            var action = _session.TamponadeConfirmed ? CriticalAction.Repair : CriticalAction.Scan;
            string caption = action == CriticalAction.Scan ? "Scan chest" : ClinicSession.TamponadeRepairCaption;
            string issue = CriticalEquipmentIssue(action) ?? _session.CriticalActionIssue(action,BodyPart.Chest) ??
                CriticalStockIssue(action,ClinicSession.StockFor(action));
            if (ProcedureControl(rect,Texts.T(caption),active,issue,tone:ProcedureTone(action))) RunCritical(action);
            if (issue != null) ReadableLabel(WardSiteField(new Rect(425,452,368,42)),Texts.T(issue),_small);
        }

        private void DrawCoronaryForearm(Rect rect, bool active)
        {
            bool showHeparin = _session.PrintAge >= 0 && _session.CoronaryTreatmentLicensed &&
                !_session.CoronaryReperfused && !_session.CoronaryTreatmentRunning;
            bool showBlueBlood = _session.ShowCoronaryBlueBlood;
            bool showPulseLift = _session.ShowSlowCoronaryPulseLift;
            Rect adjunct = rect;
            if (showHeparin && (showBlueBlood || showPulseLift))
            {
                rect.width = 176;
                adjunct.x += 184;
                adjunct.width -= 184;
            }
            string heparinIssue = showHeparin ? DrawCoronaryHeparin(rect,active) : null;
            string adjunctIssue = showBlueBlood ? DrawCoronaryBlueBlood(adjunct,active) :
                showPulseLift ? DrawPulseLift(adjunct,active) : null;
            string issue = adjunct.Contains(_pointer) ? adjunctIssue ?? heparinIssue : heparinIssue ?? adjunctIssue;
            if (issue != null) ReadableLabel(WardSiteField(new Rect(425,452,368,42)),Texts.T(issue),_small);
        }

        private string DrawCoronaryHeparin(Rect rect, bool active)
        {
            const CriticalAction action = CriticalAction.GiveHeparin;
            string issue = CriticalEquipmentIssue(action) ?? _session.CriticalActionIssue(action,_selectedPart);
            if (issue == null && !CriticalStock("heparin")) issue = "A sealed pack and a syringe are needed.";
            if (ProcedureControl(rect,Texts.T("Heparin"),active,issue))
                OpenMedicineTray("heparin");
            return issue;
        }

        private string DrawCoronaryBlueBlood(Rect rect,bool active)
        {
            if (WardBloodConsole)
            {
                ReadableLabel(rect,Texts.T(WardBloodGuide),_small);
                return null;
            }
            const CriticalAction action = CriticalAction.Biogel;
            string issue = CriticalEquipmentIssue(action) ?? _session.CriticalActionIssue(action,_selectedPart);
            if (issue == null && !CriticalStock(ClinicSession.StockFor(action))) issue = "A sealed Blue Blood bag is needed.";
            if (ProcedureControl(rect,Texts.T("Blue Blood"),active,issue))
            {
                _criticalOpen = true;
                _criticalPage = 2;
                SelectCriticalTreatment(action);
            }
            return issue;
        }
    }
}
